using System;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Avatar;

// Original, deterministic pixel robot. This fixture uses no game assets or requests.
internal static class Sample
{
    private const int Ink = 0x183349, Deep = 0x295270, Shade = 0x6FB8BA, Teal = 0x20B8A5,
        Snow = 0xFAFFF4, Mist = 0xDCF3EA, Gold = 0xFFB343, Orange = 0xF26B37, Glow = 0x76FFDF;

    // Profile names of the first two robots predate the larger roster.
    private readonly record struct Palette(string Id, string Name, int Body, int Shadow, int Light,
        int Cheeks, int Lamp, int Panel, int Rim, int Outline);
    private static readonly Palette[] Robots =
    [
        new("mint", "민트 로봇", Teal, Shade, Glow, Orange, Gold, Mist, Deep, Ink),
        new("violet", "보라 로봇", 0x9164D9, 0xAF96DC, 0xFFE193, 0xE44981, 0xFF91BC, 0xEADFFB, 0x59406E, 0x392552),
        new("sky", "하늘 로봇", 0x3289D6, 0x81BCE8, 0x8CEAFF, 0xF5894A, 0xFFE393, 0xD8ECFF, 0x345EA0, 0x1F3259),
        new("apricot", "살구 로봇", 0xEF8540, 0xEEAC7B, 0xFFE59C, 0xF05557, 0x96ECD4, 0xFFE7CE, 0xA65A38, 0x53302A),
        new("lime", "라임 로봇", 0x8BAC32, 0xAED36C, 0xDFFF95, 0xF47445, 0xFFD349, 0xECF5D4, 0x516C3A, 0x263B2C),
        new("pink", "분홍 로봇", 0xEB638F, 0xECA2B7, 0xFFC4E5, 0xFA704E, 0x81EFE6, 0xFFE1EA, 0x8C3C67, 0x502340)
    ];
    internal static string Name(int index) => Robots[index].Name;
    internal static string Identity(int index) => "demo/" + Robots[index].Id;
    public static Frame Make(Slot slot, bool violet = false) => Make(slot, violet ? 1 : 0);

    public static Frame Make(Slot slot, int sampleIndex)
    {
        var robot = Robots[sampleIndex];
        int id = slot.Motion.Id, index = slot.Index;
        int[] pixels = System.Buffers.ArrayPool<int>.Shared.Rent(90000);
        Array.Clear(pixels, 0, 90000);
        try { return Draw(slot, robot, id, index, pixels); }
        finally { System.Buffers.ArrayPool<int>.Shared.Return(pixels); }
    }

    private static Frame Draw(Slot slot, Palette robot, int id, int index, int[] pixels)
    {
        int unit = 2;
        bool ghost = id >= 34, prone = id is 4 or 12 or 33 or 37;
        bool walking = id is 2 or 3 or 34, sitting = id is 7 or 41, climbing = id is 8 or 9 or 38 or 39;
        bool jumping = id is 5 or 6 or 36 or 40;
        bool attack = id is >= 13 and <= 32 || id is 12 or 37;
        int phase = new[] { 0, 1, 0, -1, 0 }[index];
        int stride = walking ? new[] { -5, 0, 5, 1 }[index] : 0;
        int bob = walking ? index % 2 : index == 1 ? 1 : 0;
        int cx = 150, cy = 200 - unit * ((jumping ? 10 : 0) + (ghost ? 4 : 0) + bob);
        if (prone) cy += unit * 3;
        else if (sitting) cy += unit * 4;
        else if (attack) cx -= (index == 1 ? 4 : 0) * unit;

        void Box(int x, int y, int w, int h, int color)
        {
            color = color switch
            {
                Teal => robot.Body, Shade => robot.Shadow, Glow => robot.Light, Orange => robot.Cheeks,
                Gold => robot.Lamp, Mist => robot.Panel, Deep => robot.Rim, Ink => robot.Outline, _ => color
            };
            for (int row = cy + y * unit; row < cy + (y + h) * unit; row++)
                for (int col = cx + x * unit; col < cx + (x + w) * unit; col++)
                    if ((uint)row < 300 && (uint)col < 300)
                        pixels[row * 300 + col] = unchecked((int)0xFF000000) | color;
        }
        void Tile(int x, int y, int w, int h, int color, int radius = 1)
        {
            Box(x + radius, y, w - 2 * radius, h, color);
            Box(x, y + radius, w, h - 2 * radius, color);
            if (radius >= 3) Box(x + 1, y + 1, w - 2, h - 2, color);
        }
        void Spark(int x, int y, int color)
        {
            Box(x, y - 2, 1, 5, color);
            Box(x - 2, y, 5, 1, color);
        }
        void Boot(int x, int y)
        {
            Tile(x, y, 9, 6, Ink);
            Tile(x + 1, y + 1, 7, 3, Snow);
            Box(x + 2, y + 3, 6, 1, Shade);
        }
        if(id==3)stride+=index==0?-1:index==2?1:0;
        if (climbing)
        {
            Box(-6, -48, 2, 48, Shade);
            if (id is 8 or 38)
            {
                Box(6, -48, 2, 48, Shade);
                for (int y = -43; y < 0; y += 8) Box(-4, y, 10, 1, Shade);
            }
        }
        if (jumping || ghost)
        {
            Spark(19, -20 + phase * 4, Teal);
            Spark(-19, -6 - phase * 4, Gold);
        }
        if (!prone)
        {
            Tile(-8, -13, 16, sitting ? 9 : 10, Ink);
            if (!ghost)
            {
                // The body bobs, but the planted boot remains on the 200px baseline.
                int ground = id is 0 or 2 ? bob : 0;
                Boot(1 - stride, -6 + ground - (index == 3 || jumping ? 2 : 0) - (sitting ? 4 : 0));
                Boot(-9 + stride, -6 + ground - (index == 1 && walking || climbing ? 2 : 0) - (sitting ? 4 : 0));
            }
            else Tile(-6 + phase, -6, 10, 5, Shade);
        }
        else Boot(16, -18);
        // Backpack, scarf tails and chassis.
        Tile(6, -20, 7, 11, Ink);
        Tile(7, -19, 5, 8, Teal);
        var tailY = -18 - Math.Abs(stride) / 2 - phase;
        Tile(6, tailY, 13, 5, Ink);
        Box(8, tailY + 1, 10, 3, Orange);
        Box(15, tailY + 1, 2, 3, Gold);
        Tile(-8, -19, 16, 13, Ink, 2);
        Tile(-7, -18, 14, 10, ghost ? Shade : Teal);
        Box(-5, -12, 6, 3, Deep);
        Box(-4, -11, 3, 1, Glow);
        Tile(-10, -20, 21, 6, Ink);
        Box(-9, -19, 19, 3, Orange);
        Box(-8, -19, 14, 1, Gold);
        // Helmet with an amber antenna, a dark visor and lit cheeks.
        int h = -38 + (prone ? 6 : 0) - (id == 1 ? 1 : 0);
        if (prone) cx -= 8 * unit;
        Box(5, h - 5, 2, 6, Ink);
        Tile(3, h - 8, 6, 6, Ink);
        Tile(4, h - 7, 4, 4, index == 2 ? Orange : Gold);
        Box(5, h - 7, 2, 1, Snow);
        Tile(-15, h, 30, 20, Ink, 4);
        Tile(-14, h + 1, 28, 18, ghost ? Mist : Snow, 4);
        Box(-11, h + 17, 22, 2, Shade);
        Box(8, h + 3, 5, 14, Mist);
        Tile(-14, h + 5, 25, 12, Ink, 3);
        Tile(-13, h + 6, 23, 9, 0x204058, 2);
        Box(-11, h + 6, 13, 1, Deep);
        Tile(10, h + 6, 7, 10, Ink, 2);
        Tile(11, h + 7, 5, 8, Teal);
        Box(12, h + 8, 3, 4, Glow);
        foreach (int x in new[] { -10, 1 })
        {
            int eyelid = slot.Emotion switch { "E06.0" => 2, "E06.1" => 4, "E06.2" => 3, _ => (index == 2 && !walking && !attack) || id == 33 ? 3 : 0 };
            if (slot.Emotion == "E01.0" && x == 1) eyelid = 4;
            if (slot.Emotion == "E02.0") {
                Box(x-1,h+11,1,2,Glow);Box(x,h+10,3,1,Glow);Box(x+3,h+11,1,2,Glow);
                Box(x-1,h+13,4,1,Orange);
                continue;
            }
            if (slot.Emotion == "E09.0")
            {
                Box(x, h + 9, 3, 1, Glow);
                Box(x - 1, h + 10, 1, 2, Glow);
                Box(x + 3, h + 10, 1, 2, Glow);
                continue;
            }
            if (slot.Emotion == "E19.0")
            {
                for (int j = 0; j < 5; j++)
                    Box(x + (x < 0 ? 2 - Math.Abs(j-2) : Math.Abs(j-2)), h + 8 + j, 1, 1, Glow);
                continue;
            }
            if (slot.Emotion == "E03.0")
            {
                Box(x, h + 10, 3, 1, Glow);
                Box(x + 1, h + 11, 2, 5, Snow);
                continue;
            }
            if (slot.Emotion == "E04.0")
            {
                eyelid = 2;
                for (int j = 0; j < 4; j++) Box(x + j, h + 7 + (x < 0 ? j : 3 - j) / 2, 1, 1, Orange);
            }
            if (slot.Emotion == "E05.0")
            {
                Box(x + 1, h + 10, 2, 2, Snow);
                Box(x - 1, h + 13, 4, 1, Orange);
                continue;
            }
            Box(x, h + 8 + eyelid, 3, 5 - eyelid, Glow);
            if (eyelid == 0) Box(x, h + 8, 2, 2, Snow);
            Box(x - 1, h + 13, 4, 1, Orange);
        }
        Box(-5, h + 12, 3, 1, Glow);
        if (slot.Emotion == "E05.0") Tile(12, h + 2, 3, 5, Glow);
        if (slot.Emotion == "E09.0") Box(-5, h + 13, 3, 2, Glow);
        if (slot.Emotion is "E02.0" or "E01.0")
        {
            Box(-6, h + 11, 1, 1, Glow);
            Box(-2, h + 11, 1, 1, Glow);
        }
        if (prone) cx += 8 * unit;
        int arm = (jumping || climbing) ? -23 + phase * 3 : -13 - stride / 2;
        int handX = attack ? -17 - index * 2 : -12 - stride / 2;
        if(id==1){arm-=4+phase*2;handX-=3;}
        if(id==3)arm-=4;
        if(id==10){arm=-21-3*index;handX=-15;}
        if(id==11){arm=-27+phase;handX=-16;}
        if(prone){arm=-10;handX=-19;}
        Tile(handX, arm, 7, 7, Ink);
        Tile(handX + 1, arm + 1, 5, 5, Snow);
        var rightX = Math.Min(11,6 + stride);
        Tile(rightX, -13 + phase, 8, 7, Ink);
        Tile(rightX + 1, -12 + phase, 6, 5, Mist);
        Box(rightX + 2, -12 + phase, 4, 2, Snow);
        if (attack)
        {
            double angle = id >= 30 ? 0 : (id >= 24 ? .05 * (id - 26) : (index - 1) * .77 + (id % 4) * .21);
            int length = 13 + (id % 5) * 2;
            for (int j = 0; j < length; j++)
            {
                int x = handX - (int)Math.Round(j * Math.Cos(angle));
                int y = arm + 2 + (int)Math.Round(j * Math.Sin(angle));
                Box(x, y, 2, 3, Ink);
                Box(x, y + 1, 2, 1, Gold);
            }
            Spark(handX - length - index, arm - 1 - id % 3, Orange);
        }
        if (id==10) {
            Spark(-20, -19 - index * 6,Glow);
            Spark(19,-24-index*6,Gold);
        }
        if(slot.Emotion=="E05.0"){
            Tile(-19,-42,5,11,Ink);
            Box(-18,-41,3,6,Gold);Box(-18,-34,3,2,Gold);
        }
        if (id==11) {
            int y=-46-(index==1?2:0);
            Tile(-22,y,9,12,Ink);Box(-20,y+1,5,2,Gold);Box(-17,y+3,2,3,Gold);
            Box(-19,y+5,3,2,Gold);Box(-19,y+7,2,1,Gold);Box(-19,y+9,2,2,Gold);
        }
        // Five small indicators identify the active diagnostic motion variant.
        for (int i = 0; i < 6; i++)
            Box(-8 + 2 * i, h + 2, 1, 2, (id & (1 << i)) == 0 ? Shade : Orange);
        return new Frame(BitmapSource.Create(300, 300, 96, 96, PixelFormats.Bgra32, null, pixels, 1200), slot.Compact) { IsSample = true };
    }
}
