using System;

namespace Avatar;

// Three rooms on a 168 x 180 grid. Only opaque BGRA pixels are painted,
// and only the interior palette and window views change with the light.
internal static class Cottage
{
    public const int Width=HomeRoom.Width/2,Height=HomeRoom.Height/2;
    private static readonly Lazy<byte[]>[] rooms=[
        new(()=>new Room(0).Draw()),new(()=>new Room(1).Draw()),
        new(()=>new Room(2).Draw()),new(()=>new Room(3).Draw())
    ];
    public static ReadOnlySpan<byte> Pixels=>PixelsFor(0);
    public static ReadOnlySpan<byte> PixelsFor(int phase)=>rooms[(uint)phase<rooms.Length?phase:0].Value;

    private sealed class Room(int phase)
    {
        private readonly byte[] pixels=new byte[Width*Height*4];
        private const int Ink=0x39263D,Bark=0x653545,Wood=0x995042,Cedar=0xC37246,
            Amber=0xEE9E54,Butter=0xFFD87E,Cream=0xFFF1BB,White=0xFFFADB,
            Fir=0x21424B,Sea=0x296265,Blue=0x458B83,Mint=0x88C696,
            Leaf=0xD54B3D,Tangerine=0xFF8439,Lime=0xCDD873;
        private int Light(int night,int dawn,int day,int dusk)=>phase switch {
            1=>dawn,2=>day,3=>dusk,_=>night
        };
        private int Wall=>Light(0x955144,0xE8AC69,0xF9D38A,0xC9754A);
        private int Shade=>Light(0x693B43,0xC07C52,0xD89D65,0xA95142);
        private int Glow=>Light(0xFCA845,0xFFD897,0xFFF1BD,0xFEC160);
        private void Paint(int x,int y,int w,int h,int color)
        {
            for(int j=0;j<h;j++)
            {
                int p=((y+j)*Width+x)*4;
                for(int i=0;i<w;i++,p+=4)
                {
                    pixels[p]=(byte)color;
                    pixels[p+1]=(byte)(color>>8);
                    pixels[p+2]=(byte)(color>>16);
                    pixels[p+3]=255;
                }
            }
        }
        private void Dot(int x,int y,int color)=>Paint(x,y,1,1,color);
        private void Line(int x,int y,int w,int color)=>Paint(x,y,w,1,color);
        private void Box(int x,int y,int w,int h,int color,int radius=1)
        {
            for(int j=0;j<h;j++)
            {
                int d=Math.Max(0,radius-Math.Min(j,h-1-j));
                Line(x+d,y+j,w-2*d,color);
            }
        }

        // The upper windows share a single vista. Only the sky within
        // each arch changes, leaving its frame and the silhouette fixed.
        private static int Curve(int y,int r)=>y>=r ? 0 :
            r-(int)Math.Round(Math.Sqrt(r*r-(r-y-.5)*(r-y-.5)));
        private static bool Disk(int x,int y,int r)=>x*x+y*y<=r*r;
        private static bool Cloud(int x,int y)=>y<=0 && (Disk(x+6,y,3) ||
            Disk(x+2,y,5) || Disk(x-3,y,3) || Disk(x-6,y,1) || y==0 && Math.Abs(x)<11);
        private int Sky(int x,int y,int bottom,bool high)
        {
            int hill=bottom-y;
            if(high && (x<50 || x>132))
            {
                int dx=Math.Abs((x+6)%9-4);
                int tree=13+((x+6)/9*7)%5;
                if(hill<=tree-dx*2 && (dx<3 || hill<tree-5))
                    return Light(0x2C385B,0x78A086,0x40947B,0x5C486C);
            }
            if(hill<=2+Math.Abs((x+7)%17-8)/2) return Light(0x334064,0x89B294,0x529E84,0x69547A);
            if(hill<=5+Math.Abs((x+13)%27-13)/2) return Light(0x555384,0xC1ABA0,0x83CFB4,0xA06C87);
            int u=x-Light(90,90,89,88),v=y-Light(24,28,23,24);
            if(high)
            {
                if(phase is 0 or 3)
                {
                    if(Disk(u,v,6) && !Disk(u-3,v+2,5))return Disk(u,v,5)?White:Butter;
                }
                else
                {
                    if(Disk(u,v,4))return White;
                    if(Disk(u,v,6))return phase==1 ? 0xFFAF5E : 0xFFDD61;
                    if(Math.Abs(u)+Math.Abs(v)==8 && (u==0 || v==0))return Cream;
                }
            }
            int band=hill/6;
            if(phase==0 || phase==3)
            {
                if(!high || Math.Abs(u)>8 || Math.Abs(v)>8)
                {
                    if((x*37+y*53)%163==0)return White;
                    if((x*19+y*9)%107==0)return 0xD0B7F7;
                    int sx=(x+17)%28-14,sy=y-8*(x/28%2)-bottom+25;
                    if(Math.Abs(sx)+Math.Abs(sy)<=1)return sx==sy ? White:Butter;
                }
                if(phase==0)return band switch {>=5=>0x202A58,4=>0x2B3C72,3=>0x405389,2=>0x6269A6,_=>0x8574A4};
            }
            bool cloud=high ? Cloud(x-47,18-hill) || Cloud(x-69,25-hill) ||
                Cloud(x-125,21-hill) || Cloud(x-102,12-hill) :
                Cloud((x+bottom*2)%47-23,16-hill);
            if(cloud)return phase switch {1=>0xFFF4DD,3=>0xFFB789,_=>White};
            if(phase==3)return band switch {>=5=>0x554A80,4=>0x746099,3=>0xAD689B,2=>0xD68390,_=>0xF9B974};
            if(phase==1)return band switch {>=5=>0x9CBDE6,4=>0xC6CCE5,3=>0xFBD5BB,2=>0xFEDDA8,_=>0xFFEDB8};
            return band switch {>=5=>0x53A0DD,4=>0x6BB9E8,3=>0x89D5FA,2=>0xAFE3F4,_=>0xCAEFED};
        }
        private void Window(int x,int y,int w,int h,bool high=false)
        {
            for(int k=0;k<4;k++)
            {
                int tint=k switch {0=>Ink,1=>Cedar,2=>Glow,_=>Bark};
                int r=Math.Min(14,w/2)-k;
                for(int j=k;j<h;j++)
                {
                    int pad=k+Curve(j-k,r);
                    Line(x+pad,y+j,w-2*pad,tint);
                }
            }
            for(int j=4;j<h;j++)
            {
                int pad=4+Curve(j-4,Math.Min(14,w/2)-4);
                for(int i=x+pad;i<x+w-pad;i++)Dot(i,y+j,Sky(i,y+j,y+h,high));
            }
            Paint(x-1,y+h,w+2,3,Bark);
            Line(x-1,y+h,w+2,Glow);
            Line(x,y+h+1,w,Amber);
        }

        private void Panel(int y,int h)
        {
            Paint(10,y,148,h,Shade);
            for(int i=0;i<14;i++)
            {
                int x=14+i*10;
                Paint(x,y+2,9,h-2,Wall);
                Paint(x,y+2,1,h-2,Light(0xB86242,0xF7C680,0xFFE4A1,0xE2884D));
                int mark=y+(i*11+7)%(h-10)+4;
                Line(x+3,mark,3,Shade);
                Dot(x+6,mark-1,Shade);
            }
        }
        private void Beam(int x,int y,int w)
        {
            Box(x,y,w,7,Ink);
            Paint(x+1,y+1,w-2,4,Wood);
            Line(x+1,y+1,w-2,Amber);
            Line(x+2,y+2,w-4,Cedar);
            Line(x+1,y+5,w-2,Bark);
            for(int i=x+5;i<x+w-5;i+=15)
            {
                Line(i-2,y+3,5,Bark);
                Line(i-1,y+4,3,Cedar);
                Dot(i,y+3,Amber);
            }
        }
        private void Pillar(int x)
        {
            Paint(x-1,15,12,155,Ink);
            Paint(x,15,10,155,Wood);
            Paint(x+1,15,8,155,Shade);
            Paint(x+2,15,6,155,Light(0xDB9961,0xFFD498,0xFFE5AE,0xF5B06B));
            Paint(x+3,15,2,155,Glow);
            for(int y=23;y<166;y+=17)
            {
                Line(x+1,y,4,Wood);
                Line(x+3,y+1,3,Amber);
                Line(x+6,y+7,3,Wood);
                Dot(x+5,y+8,Cedar);
                Line(x+1,y+12,2,Shade);
            }
            for(int y=15;y<=171;y+=52)
            {
                Box(x-2,y-1,14,7,Ink);Paint(x-1,y,12,5,Wood);
                Line(x-1,y,12,Amber);Line(x-1,y+4,12,Cedar);
                Box(x+3,y+1,4,3,Amber);Line(x+4,y+1,2,Butter);
            }
        }

        // Room props use the same limited inks as the cutaway. Each cell
        // is a source pixel; spaces let the window or shelf show through.
        private void Inlay(int x,int y,ReadOnlySpan<string> rows)
        {
            for(int j=0;j<rows.Length;j++)
            for(int i=0;i<rows[j].Length;i++)
            {
                char c=rows[j][i];
                if(c==' ')continue;
                Dot(x+i,y+j,c switch {
                    '#'=>Ink,'b'=>Bark,'w'=>Wood,'o'=>Cedar,'a'=>Amber,'g'=>Butter,'c'=>Cream,
                    't'=>Fir,'s'=>Sea,'l'=>Lime,'v'=>0x688ABA,'p'=>0xB6DFF0,
                    'r'=>Leaf,'f'=>Tangerine,'*'=>White,_=>Blue
                });
            }
        }

        private void Telescope()
        {
            for(int j=0;j<25;j++)
            {
                int y=36+j,d=j*5/12;
                for(int a=-1;a<=1;a++)
                {
                    int x=29+d*a;
                    Line(x-1,y,3,Ink);
                    Dot(x,y,j is 6 or 21 ? Butter : j>21 ? Wood:Amber);
                }
            }
            Box(24,46,11,3,Bark);
            Line(25,46,9,Cedar);
            // Rotate the brass tubes and glass by the same 1:2 slope.
            for(int y=17;y<41;y++)
            for(int x=11;x<47;x++)
            {
                int u=2*(x-16)+y-24,v=2*(y-24)-x+16;
                if(u<0 || u>72)continue;
                int radius=u switch { <10=>15,<31=>12,<37=>13,<49=>9,
                    <56=>10,<65=>6,_=>7 };
                if(Math.Abs(v)>radius)continue;
                int c=u switch
                {
                    <2 or 9 or 10 or 30 or 31 or 36 or 37 or 48 or 49 or 55 or 56
                        or 64 or 65 or 71 or 72=>Ink,
                    <9 or >=32 and <36 or >=50 and <55 or >65=>v<0 ? Cream : Amber,
                    >=57=>v<-2 ? Mint:v>2 ? Fir:Sea,
                    _=>v<-6 ? Cedar:v<-2 ? Butter:v<4 ? Amber:v<7 ? Cedar:Wood
                };
                Dot(x,y,Math.Abs(v)>=radius-1 ? Ink:c);
            }
            Inlay(11,18,[
                "      ###","     #*pv#","    #**pps#","   #**ppps#",
                "  #**ppps#","  #*pppvs#"," #ppppvv#"," #pppvs#",
                "#pppvs#","#ppvs#","#vvs#"," ###"
            ]);
            Box(25,32,9,10,Ink,2);
            Box(26,33,7,7,Wood,2);
            Box(27,33,5,5,Butter);
            Box(28,34,3,3,Amber);
            Dot(29,35,Bark);
        }
        private void Globe()
        {
            Box(135,57,15,5,Bark);
            Line(136,58,13,Amber);
            Line(136,59,13,Cedar);
            Inlay(133,38,[
                "      ##    #",
                "    ##gg## #a#",
                "   #gg##p#aga#",
                "  #g##pvpllg##",
                " #g#vppvlllvs##",
                " #g#pllpvllvss#",
                "#a#pllllvvvvss#",
                "#a#vvllvvvllss#",
                "#a#vvlvvvlllst#",
                "#a#svvvvvllsst#",
                " #g#svvvvvvst#",
                " #ga#slvsstt#",
                "  #gw#stttt#",
                "   #gb#####",
                "    #gagaaa#",
                "     ###g##",
                "       #a#",
                "      ##g##",
                "    ##gagag##",
                "    #########"
            ]);
        }

        private void Attic()
        {
            int y=(int)HomeRoom.Anchor(4).Y/2;
            Window(22,14,50,40,true);
            Window(69,10,43,44,true);
            Window(109,14,39,40,true);
            // A continuous padded window seat with two loose star pillows.
            Box(36,y-3,106,11,Ink,2);
            Paint(37,y,104,6,Wood);
            Box(37,y-4,104,9,Fir,2);
            Box(38,y-3,102,6,Sea,2);
            Box(40,y-3,99,4,Blue);
            Line(41,y,97,Mint);
            Line(40,y+4,98,Amber);
            for(int i=0;i<2;i++)
            {
                int x=(int)HomeRoom.Anchor(4+i).X/2+(i==0 ? -11:11);
                Box(x-10,y-16,21,16,Fir,4);
                Box(x-9,y-15,19,14,Sea,3);
                Box(x-8,y-15,17,12,Blue,3);
                Line(x-5,y-15,11,Mint);
                Inlay(x-5,y-14,[
                    "     g","    gcg","   agcga","ggggcccgggg",
                    "  agccgga","   ggggg","   gagag","  ga   ag"
                ]);
            }
            Box(83,y-5,15,11,Ink);
            Paint(84,y-4,13,9,0x506795);
            Line(84,y-4,13,0x99B6CB);
            Line(84,y+2,13,Butter);
            for(int x=85;x<97;x+=3)Paint(x,y+3,1,3,Cream);
            for(int k=0;k<2;k++)
            {
                int x=136+7*k,b=22+5*k;
                Paint(x,14,1,b-14,Bark);
                Inlay(x-3,b,["   g","  gcg","agcccga"," agcga"," aggga"," a   a"]);
            }
        }

        private void OpenBook(int x,int y)
        {
            Inlay(x-10,y-11,[
                "  ######     ######",
                " #******## ##******#",
                " #*ccccc*c#c*ccccc*#",
                " #*coooc*c#c*ooooc*#",
                "#*ccccccc*#*ccccccc*#",
                "#*coooocc*#*coooocc*#",
                "#*ccccccc*#*ccccccc*#",
                "#*cccccaa*#*aaccccc*#",
                "#*aaaaacccgccaaaaaa*#",
                "#aaggggaaw#waaggggaa#",
                " #rrrrrrr###rrrrrrr#",
                "  ####### r #######",
                "          r"
            ]);
        }
        private void Quill()
        {
            Inlay(130,80,[
                "             #####",
                "           ##*pp#",
                "          #**ppp#",
                "         #**ppv#",
                "        #**ppv##",
                "       #**pp##",
                "       #*pppv#",
                "      #*pppv#",
                "      #ppvp#",
                "     #ppvv#",
                "     #pv##",
                "     #v#",
                "    #g#",
                "    #a#",
                "  #######",
                "  #aggga#",
                "   #sss#",
                "  #pvsst#",
                " #ppvssst#",
                " #pvgggst#",
                " #svgggst#",
                " #tsssstt#",
                "  #######"
            ]);
        }
        private void Study()
        {
            int y=(int)HomeRoom.Anchor(2).Y/2;
            Window(61,70,46,33);
            // The whole back wall is fitted with shallow bookcases.
            for(int i=0;i<2;i++)
            {
                int x=18+i*89;
                Shelf(x,84,43);Shelf(x,98,43);
                Paint(x+21,72,2,26,Wood);
                Paint(x+22,72,1,26,Amber);
            }
            Box(19,y-11,131,16,Bark);
            for(int i=0;i<5;i++)
            {
                int x=21+i*26;
                Box(x,y-9,24,11,Wood);
                Box(x+1,y-8,22,8,Cedar);
                Line(x+2,y-7,20,Amber);
                Box(x+9,y-6,6,4,Bark);
                Line(x+10,y-5,4,Butter);
            }
            Beam(17,y-11,134);
            Line(18,y-11,132,Butter);
            OpenBook(84,y-10);
            for(int i=0;i<2;i++)
            {
                int x=(int)HomeRoom.Anchor(2+i).X/2;
                // Slim oak reading chairs, slatted backs and indigo pads.
                for(int j=-2;j<=2;j++)
                {
                    int u=x+j*7;
                    Paint(u-2,y-20,5,25,Ink);
                    Paint(u-1,y-20,3,24,Wood);
                    Paint(u-1,y-19,1,20,Amber);
                    if(Math.Abs(j)==2)Box(u-2,y-24,5,5,Bark);
                }
                Box(x-17,y-22,35,8,Ink,2);
                Box(x-16,y-21,33,6,Cedar,2);
                Line(x-15,y-21,31,Amber);
                Line(x-13,y-17,27,Wood);
                Box(x-3,y-20,7,4,Bark);
                Line(x-2,y-19,5,Butter);
                Box(x-19,y-3,39,10,Ink,2);
                Box(x-18,y-2,37,6,0x544D79);
                Box(x-17,y-2,35,4,0x8580BD);
                Line(x-16,y,33,0xD1BFE6);
                Line(x-17,y+4,35,Cedar);
            }
            Quill();
            Plant(38,99);
        }

        private void Lamp(int x,int y,int drop)
        {
            int bottom=y+drop;
            Paint(x,y,1,drop,Bark);
            bool lit=phase is 0 or 3;
            Box(x-4,bottom-2,9,10,Ink,2);
            Box(x-3,bottom-1,7,8,lit ? Tangerine:Blue,2);
            Box(x-2,bottom-1,5,7,lit ? Butter:Mint);
            if(lit)
            {
                Line(x-1,bottom+4,3,Amber);
                Paint(x-1,bottom+1,3,3,White);
                Dot(x,bottom,Cream);
                Dot(x-6,bottom+3,Amber);Dot(x+6,bottom+3,Amber);Dot(x,bottom+10,Butter);
            }
            else Paint(x-1,bottom+1,1,3,Cream);
            Box(x-5,bottom-4,11,5,Ink,2);
            Line(x-3,bottom-2,7,Wood);
            Line(x-2,bottom-3,5,Amber);
            Line(x-4,bottom-1,9,Cedar);
            Line(x-2,bottom+6,5,Cedar);
            Line(x-1,bottom+7,3,Wood);
            Dot(x,bottom+8,Amber);Dot(x,bottom-5,Amber);
        }
        private void Sprig(int x,int y,int direction,int dark,int light)
        {
            for(int i=0;i<6;i++)
            {
                int off=direction*i;
                int w=i is 0 or 5 ? 1 : i is 1 or 4 ? 2 : 3;
                Paint(x+off,y-i/2-w,1,w,dark);
                Dot(x+off,y-i/2-w,light);
            }
        }
        private void Plant(int x,int y)
        {
            Box(x-6,y-6,13,8,Bark,2);
            Box(x-5,y-5,11,6,Cedar,2);
            Paint(x-4,y-5,2,4,Amber);
            Paint(x-6,y-6,13,3,Wood);
            Line(x-6,y-6,13,Glow);
            Line(x-5,y-5,11,Amber);
            for(int i=-1;i<=1;i++)
            {
                int tx=x+3*i,ty=y-9-2*(1-Math.Abs(i));
                Paint(tx,ty-1,1,y-ty-5,Fir);
                Sprig(tx,ty,i==1?1:-1,Sea,Mint);
                Sprig(tx,ty+2,i==-1?-1:1,Blue,Lime);
            }
            Box(x-2,y-16,5,5,Cream,2);
            Line(x-1,y-15,2,White);
            Dot(x,y-14,Tangerine);
        }

        private void Tea()
        {
            // A glazed pot and a steaming cup on the end table.
            Box(122,159,29,10,Ink);
            Paint(123,160,27,7,Wood);Line(123,160,27,Amber);
            Line(124,162,25,Cedar);
            for(int x=125;x<=145;x+=10)Dot(x,164,Butter);
            Inlay(125,138,[
                "             ##",
                "            #gg#",
                "         ###aaaa##",
                "        #gccccccgg#",
                "       #gcc****ccag#",
                " ####   ##gggggga##",
                " #*cg# #cc******ccg####",
                "  #*cg#cc********ccg#cc#",
                "   #*gcc**********cg#gg#",
                "   #**cc***rrrr***cg# c#",
                "    #*cc**rfrrfr**cg#gc#",
                "    #ccc**rrrrrr**cg#g#",
                "    #gcc***rrrr***cg##",
                "     #gcc***rr***cg#",
                "     #aggcccccccggg#",
                "      #gaaaaaaaaaa#",
                "       ##bbbbbbbb#",
                "        #gggggggg#",
                "         ########"
            ]);
            Inlay(121,149,[
                "     ##########",
                "    #*wbbbbwwcg#",
                " #####*cccccccg#",
                "#*cc#**cccccggg#",
                "#c  #**ccccccgg#",
                "#g  #ppppppvvvg#",
                " #gc##*cccgggg#",
                "  ### #ggggga#",
                "     ##bbbbbb##",
                "  ###**********##",
                "   #ccccccccccgg#",
                "    ############"
            ]);
            Inlay(123,139,["   c","  *","  *","   *","    c","    *","   *","   *"]);
            Inlay(129,142,["  c","   *","   c","  *","  *"]);
        }
        private void Dice()
        {
            Inlay(13,154,[
                "      ###","  ####ff##"," #fffrfrrr#"," #f**rrrrb#",
                "#fr**rrrb#","#frrrrrrb#","#rrrrrbb#"," #rr**bb#",
                " #rb**bb#"," #bbbbb#","  #####"
            ]);
            Inlay(20,157,[
                "  ########"," #*******c#","#*cccccgggg#","#*##cc##g#g#",
                "#*##cc##ggg#","#*cc##ccggg#","#*##cc##ggg#","#*##cc##g#g#",
                "#*ccccccggg#"," #gggggaaa#","  ########"
            ]);
        }
        private void Board()
        {
            // The pieces sit in the gap between the two living-room seats.
            Box(65,150,27,16,Ink,2);
            Paint(66,151,25,13,Wood);
            for(int x=68;x<=86;x+=18)Paint(x,164,3,5,Bark);
            Box(65,148,27,14,Ink,2);
            Box(66,149,25,12,Amber);
            for(int j=0;j<5;j++)
            for(int i=0;i<7;i++)
                Paint(68+3*i,150+2*j,3,2,(i+j)%2==0 ? Cream : Fir);
            Line(68,163,21,Cedar);
            for(int i=0;i<2;i++)
            {
                int x=74+8*i,y=146+i*4;
                Box(x-2,y,5,5,Ink);
                Paint(x-1,y+3,3,3,Ink);
                Box(x-3,y+5,7,3,Ink);
                Box(x-1,y+1,3,3,i==0 ? Leaf:Blue);
                Paint(x,y+3,1,3,i==0 ? Tangerine:Mint);
                Line(x-2,y+6,5,i==0 ? Leaf:Blue);
                Dot(x,y+1,Cream);
            }
        }
        private void Lounge()
        {
            int y=(int)HomeRoom.Anchor(0).Y/2;
            Window(33,122,90,28);
            for(int side=-1;side<=1;side+=2)
            {
                // Curtains tied back above a single low, rolled-arm sofa.
                for(int i=0;i<25;i++)
                {
                    int w=7+Math.Max(0,10-i)+Math.Max(0,i-17)/2;
                    int x=78+(side<0 ? -44:45-w);
                    Line(x,124+i,w,Bark);
                    Line(x+1,124+i,w-2,i is 15 or 16 ? Amber:Leaf);
                    Dot(x+w/2,124+i,i is 15 or 16 ? Cream:Tangerine);
                }
            }
            Lamp(78,120,10);
            Box(29,y-23,99,28,Ink,6);
            Box(30,y-22,97,26,0xA03F47,5);
            Box(31,y-21,95,24,0xD95851,5);
            Box(33,y-20,91,18,0xE77358,4);
            Line(37,y-21,83,0xFFC581);
            for(int dx=40;dx<118;dx+=6)
            {
                int b=y-15+(dx%4==0 ? 0:5);
                for(int a=-1;a<=1;a+=2)
                {
                    Dot(dx+a,b-1,0xC35346);
                    Dot(dx+2*a,b-2,0xC35346);
                    Dot(dx+a,b+1,0xC35346);
                }
                Dot(dx,b,Bark);Dot(dx,b-1,Amber);Dot(dx,b+2,0xFFA76E);
            }
            Box(27,y-4,103,12,Ink,3);
            for(int i=0;i<2;i++)
            {
                int x=(int)HomeRoom.Anchor(i).X/2;
                Box(x-24,y-4,49,10,0xA8424A,2);
                Box(x-23,y-3,47,6,0xE5654C,2);
                Line(x-21,y,43,0xFFC27C);
                Line(x-21,y+4,43,Wood);
                int roll=i==0 ? x-21:x+21;
                Box(roll-5,y-12,11,19,Ink,3);
                Box(roll-4,y-11,9,17,0xA8424A,3);
                Box(roll-4,y-11,9,9,0xE5654C,3);
                Box(roll-3,y-10,7,6,0xFF9E68,2);
                Box(roll-2,y-9,5,5,0xB84B46,2);
                Line(roll-1,y-8,3,Amber);
                Dot(roll,y-7,Butter);
            }
            Board();
            Tea();
        }

        private void Shelf(int x,int y,int w)
        {
            ReadOnlySpan<int> colors=[0xD78650,0x949ACD,0x529F8D,0xD05249,0x7C87A8,0xFFBC64];
            Box(x-1,y-14,w+2,17,Bark,2);
            Paint(x,y-12,w,11,Ink);
            for(int i=0;i<(w-1)/3;i++)
            {
                int b=x+1+3*i,h=6+(x+7*i)%5;
                Paint(b,y-h,2,h,colors[(i+x)%colors.Length]);
                Line(b,y-h+2,2,Butter);
                Dot(b,y-2,Wood);
            }
            Line(x,y-13,w,Amber);
            Line(x-1,y,w+2,Glow);
            Line(x,y+1,w,Cedar);
        }
        private void Ladder(int x,int y)
        {
            // Short sloping ladders follow the stagger of the upper rooms.
            for(int j=0;j<54;j++)
            {
                int foot=x-j/9;
                if(j%6 is 0 or 1 or 2)
                {
                    Line(foot,y+j,15,(j%6) switch {0=>Butter,1=>Cedar,_=>Bark});
                }
                for(int a=0;a<=13;a+=13)
                {
                    Line(foot+a-1,y+j,5,Ink);
                    Line(foot+a,y+j,3,Wood);
                    Dot(foot+a,y+j,Amber);
                    if(j%6==0)Dot(foot+a+1,y+j,Butter);
                }
            }
            Box(x-2,y-3,6,5,Bark);Box(x+11,y-3,6,5,Bark);
            Line(x-1,y-2,4,Butter); Line(x+12,y-2,4,Butter);
        }

        private void Crest()
        {
            // A fan of hand-cut maple lobes above the top window.
            Box(72,0,25,16,Ink,5);
            Box(73,1,23,14,Amber,5);
            Box(74,2,21,12,Wood,4);
            Box(75,2,19,12,Fir,4);
            ReadOnlySpan<string> maple=[
                "       #       ",
                "      ###      ",
                "    # ### #    ",
                "    #######    ",
                " ##  #####  ## ",
                " ############# ",
                "  ###########  ",
                "###############",
                "    #######    ",
                "    ## # ##    ",
                "       #       ",
            ];
            for(int j=0;j<maple.Length;j++)
            for(int i=0;i<maple[j].Length;i++)
                if(maple[j][i]=='#')Dot(77+i,3+j,i==7 && j>=8?Amber:j<5?Tangerine:Leaf);
            Paint(84,4,1,6,Amber);
            for(int i=1;i<=3;i++){Dot(84-i,10-i,Tangerine);Dot(84+i,10-i,Tangerine);}
        }
        private void Eaves()
        {
            // Layered blue-green shingles, warm carved fascia underneath.
            for(int x=2;x<=165;x++)
            {
                int top=2+Math.Abs(x-84)/17,curve=x<5?5-x:x>162?x-162:0;
                Paint(x,top+curve,1,13-curve*2,Ink);
                if(curve>1)continue;
                Paint(x,top+1+curve,1,10-curve*2,Wood);
                Dot(x,top+1,Amber);
                Dot(x,top+9,Cedar);
                Dot(x,top+10,Amber);
            }
            for(int i=0;i<16;i++)
            {
                int x=4+i*10,y=3+Math.Abs(x-79)/17;
                Box(x-1,y,12,8,Fir,2);
                Box(x,y,10,7,Sea,2);
                Box(x+1,y,8,5,Blue);
                Line(x+2,y,6,Mint);
                Line(x+1,y+2,3,Mint);
                Line(x+2,y+6,6,Fir);
            }
            for(int x=8;x<160;x+=148)
            {
                Box(x-4,9,12,8,Ink,3);
                Box(x-3,10,10,6,Wood,2);
                Box(x-2,10,8,4,Amber,2);
                Line(x,10,4,Cream);
            }
            for(int d=-1;d<=1;d+=2)
            {
                Sprig(84+d*12,10,d,Fir,Mint);
                Sprig(84+d*13,12,d,Sea,Lime);
                Box(84+d*13-1,8,3,3,Leaf);
                Dot(84+d*13,8,Butter);
            }
            Crest();
        }
        public byte[] Draw()
        {
            Box(5,10,158,168,Ink,6);
            Box(6,11,156,165,Bark,4);
            for(int row=0;row<HomeRoom.Levels;row++)
            {
                int y=(int)HomeRoom.Anchor(2*row).Y/2;
                Panel(y-42,48);
                Paint(10,y-3,148,11,Wood);
                Line(10,y-3,148,Amber);
                Line(10,y+3,148,Cedar);
                Beam(5,y+6,158);
            }

            Pillar(7);Pillar(151);
            Attic();Study();Lounge();
            Ladder(19,62);Ladder(18,114);
            Telescope();Globe();Dice();
            Beam(1,171,166);
            Box(6,177,156,3,Ink);
            Line(10,177,148,Wood);
            Eaves();
            return pixels;
        }
    }
}
