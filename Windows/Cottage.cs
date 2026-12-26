using System;

namespace Avatar;

// Three open-air decks in a maple tree. The four palettes share one binary
// alpha mask, so a change of daylight never moves a pointer target.
internal static class Cottage
{
    public const int Width=HomeRoom.Width/2,Height=HomeRoom.Height/2;
    private static readonly Lazy<byte[]>[] rooms=[
        new(()=>new Painter(0).Render()),new(()=>new Painter(1).Render()),
        new(()=>new Painter(2).Render()),new(()=>new Painter(3).Render())
    ];
    public static ReadOnlySpan<byte> Pixels=>PixelsFor(0);
    public static ReadOnlySpan<byte> PixelsFor(int phase)=>rooms[(uint)phase<rooms.Length?phase:0].Value;

    // Floor pairs from the roots upward. The two ladders go down in opposite directions.
    private static readonly int[] SeatPixels=[49,163, 113,163, 59,111, 114,111, 48,59, 109,59];
    internal static ReadOnlySpan<int> Seats => SeatPixels;
    internal static ReadOnlySpan<int> Rails => [32,26, 134,141];

    private sealed class Painter
    {
        const int W = Width, H = Height;
        readonly int[] pixels = new int[W*H];
        readonly int[] bark, green, light, rope, roof;
        readonly int[][] foliage;
        readonly int sky;
        readonly int phase;
        readonly int ink;
        int random = 5139;

        public Painter(int phase)
        {
            this.phase = phase;
            bark = Tint([0x352239, 0x4c2538, 0x643037, 0x823e35, 0xa85939, 0xc9743f, 0xea9854, 0xffc876, 0xffe9a3]);
            green = Tint([0x202d3b, 0x203e44, 0x295b4b, 0x47815b, 0x73a75b, 0xacc65d, 0xe2ed81]);
            roof = Tint([0x292534,0x2a3b48,0x2b5961,0x35747b,0x51958b,0x84c2a0,0xbad79b]);
            rope = Tint([0x382135,0x713937,0xa56847,0xde9c54,0xffd777]);
            light = phase == 2
              ? [0x783236,0xb9642b,0xe98e37,0xffc050,0xffde7e,0xfff3ae,0xffffec]
              : [0x8a353b,0xd75422,0xfa7824,0xffab29,0xffd757,0xffee94,0xffffd9];
            foliage = [
                Tint([0x552137,0x7f2535,0xad3031,0xd43a22,0xf15720,0xff7a23,0xffac2a,0xffd244,0xffef88],true),
                Tint([0x4d203a,0x7a1a3a,0x982338,0xc72634,0xe83a26,0xfa542c,0xff7544,0xffac57,0xffdb77],true),
                Tint([0x702938,0x91342b,0xc85320,0xf6711b,0xff9623,0xffb72a,0xffd54a,0xffee7d,0xfffab3],true)
            ];
            ink = bark[0];
            sky = phase == 0 ? 0x88ddfa : phase == 2 ? 0xbff9e9 : 0xffd987;
        }

        int[] Tint(int[] colors,bool leaf=false)
        {
            if (phase == 2) return colors;
            for(int i=0;i<colors.Length;i++)
            {
                var c = colors[i];
                int r=c>>16, g=(c>>8)&255, b=c&255;
                var v=i*95/(colors.Length-1);
                colors[i] = phase switch {
                    0 => leaf ? Rgb(9+r*71/100+v/3, 14+g*48/100+v/5, 48+b*61/100+v/5)
                              : Rgb(4+r*44/100+v/4, 10+g*59/100+v/7, 35+b*66/100+v/6),
                    1 => Rgb(19+r*88/100, 8+g*80/100, 31+b*88/100+v/10),
                    _ => Rgb(13+r*95/100, 5+g*66/100, 22+b*66/100+v/7)
                };
            }
            return colors;
        }

        // Tiny integer drawing primitives; always one source pixel per dot.
        static int Rgb(int r,int g,int b) =>
            (Math.Clamp(r,0,255)<<16)|(Math.Clamp(g,0,255)<<8)|Math.Clamp(b,0,255);

        int Rnd(int n)
        {
            random = unchecked(random * 1664525 + 1013904223);
            return (int)(((uint)random >> 10) % n);
        }

        void P(int x,int y,int c) { if ((uint)x < W && (uint)y < H) pixels[y*W+x]=c; }
        void Box(int x1,int y1,int x2,int y2,int c)
        {
            for(int y=y1;y<=y2;y++) for(int x=x1;x<=x2;x++) P(x,y,c);
        }
        void Line(int x1,int y1,int x2,int y2,int c)
        {
            int dx=Math.Abs(x2-x1),sx=x1<x2 ? 1 : -1,dy=-Math.Abs(y2-y1),sy=y1<y2?1:-1,e=dx+dy;
            for(;;){
                P(x1,y1,c); if(x1==x2 && y1==y2) break;
                int a=2*e;
                if(a>=dy) { e+=dy; x1+=sx; }
                if(a<=dx) { e+=dx; y1+=sy; }
            }
        }
        void Stroke(int c,params int[] path)
        {
            for(int i=2;i<path.Length;i+=2) Line(path[i-2],path[i-1],path[i],path[i+1],c);
        }
        void Oval(int x,int y,int a,int b,int c)
        {
            for(int v=-b;v<=b;v++) {
                var d=(int)Math.Floor((a+0.42)*Math.Sqrt(1-v*v/((b+0.4)*(b+0.4))));
                Line(x-d,y+v,x+d,y+v,c);
            }
        }
        void Fill(int c,params int[] path)
        {
            int lo=H, hi=0;
            for(int i=1;i<path.Length;i+=2){lo=Math.Min(lo,path[i]); hi=Math.Max(hi,path[i]);}
            Span<int> hits=stackalloc int[path.Length/2];
            for (int y=lo;y<=hi;y++){
                int count=0;
                for(int i=0,j=path.Length-2; i<path.Length; j=i,i+=2){
                    int y1=path[j+1],y2=path[i+1];
                    if((y1>y)==(y2>y)) continue;
                    hits[count++]=(int)Math.Round(path[j]+(double)(path[i]-path[j])*(y-y1)/(y2-y1));
                }
                hits[..count].Sort();
                for(int i=0;i+1<count;i+=2) Line(hits[i],y,hits[i+1],y,c);
            }
            Stroke(c,path);
            Line(path[^2],path[^1],path[0],path[1],c);
        }
        void Glow(int x,int y,int radius,int power)
        {
            // Gold reflected on nearby wood. Leave the desktop behind the tree transparent.
            if (phase == 2) power/=4;
            else if (phase == 1) power/=2;
            for (int v=Math.Max(0,y-radius);v<=Math.Min(H-1,y+radius);v++)
            for (int u=Math.Max(0,x-radius);u<=Math.Min(W-1,x+radius);u++){
                var c=pixels[v*W+u];
                if(c==0) continue;
                int l=Math.Max(0,100-100*((v-y)*(v-y)+(u-x)*(u-x))/(radius*radius));
                var g=l*l*power/10000;
                if(g>0) P(u,v,Rgb((c>>16)+g,((c>>8)&255)+g*5/9,(c&255)+g/8));
            }
        }
        // Dappled maple foliage. Contiguous large value groups keep the silhouette clear even at 1x.
        void Leaf(int x,int y,int c,int d)
        {
            P(x,y-2,c); Box(x-1,y-1,x+1,y,c); P(x-2,y-2,c); P(x+2,y-2,c);
            Box(x-2,y,x+2,y,c); P(x-1,y+1,d); P(x+1,y+1,d); P(x,y+1,c); P(x,y+2,d);
        }
        void Maple(int x,int y,int c,int shade,int gleam)
        {
            string[] pattern=[
                "......*......",
                ".....*#*.....",
                "...*.*##.*...",
                "...**##**#...",
                ".*.*###*##.*.",
                ".**.##+##.**.",
                "**###*+##*###",
                "..*###+###+..",
                "...+##+##+...",
                "..++++*++++..",
                "......+......",
                ".......+.....",
                "........+...."];
            for(int i=0;i<pattern.Length;i++) for(int j=0;j<pattern[i].Length;j++)
            {
                var m=pattern[i][j];
                if(m!='.') P(x+j-6,y+i-6,m=='+'? shade : m=='*'?gleam : c);
            }
        }
        void Tuft(int x,int y,int a,int b,int variant,int value=0)
        {
            var pal=foliage[variant];
            int C(int i)=>pal[Math.Clamp(value+i,0,8)];
            // Rosettes gather in broken-edged scallops with a shaded lower rim.
            Oval(x,y,a,b,C(0));
            for(int i=0;i<a*2;i++)
            {
                double angle=Math.PI*i/a;
                int u=x+(int)(Math.Cos(angle)*(a-1)),v=y+(int)(Math.Sin(angle)*(b-1));
                Leaf(u,v+(Rnd(3)-1),C(Rnd(2)),C(0));
            }
            Oval(x,y-1,a-1,b-1,C(2));
            int bumps=Math.Max(3,(a+1)/5);
            for(int row=2;row>=0;row--)
            for(int i=0;i<bumps;i++)
            {
                double dx=(2.0*i+1)/bumps-1;
                int u=x+(int)(dx*(a-1))+Rnd(3)-1;
                int v=y+(int)((row-1)*b*.55*Math.Sqrt(1-dx*dx))+Rnd(3)-2;
                int m=5-row+(dx>0.5?-1:0)+Rnd(2)-1;
                int rx=3+Rnd(Math.Min(4,a-2)),ry=2+Rnd(Math.Max(2,b/3));
                Oval(u,v+1,rx,ry,C(m-2));
                for(int n=0;n<rx;n++) Leaf(u+Rnd(rx*2-1)-rx+1,v+Rnd(ry+1)-1,C(m-1),C(m-2));
                Oval(u-1,v-1,rx-1,ry-1,C(m));
                for(int n=0;n<rx;n++) {
                    int lx=u+Rnd(rx*2-1)-rx, ly=v-Rnd(ry+1);
                    if(n%3==0) Leaf(lx,ly,C(m+1),C(m));
                    else {Line(lx-1,ly,lx,ly,C(m+1)); P(lx+1,ly-1,C(m+2));}
                }
            }
        }
        void SmallLeaf(int x,int y,int k,int sign)
        {
            var c=foliage[k];
            P(x+3*sign,y-2,c[6]); P(x+2*sign,y-1,c[6]);P(x+sign,y-1,c[5]);
            Line(x-sign,y,x+2*sign,y,c[4]);P(x-sign,y-2,c[6]); P(x-sign,y-1,c[5]); P(x,y-1,c[5]);
            Line(x-sign,y+1,x+sign,y+1,c[3]); P(x+2*sign,y+1,c[6]);P(x-sign,y+2,c[2]); P(x-2*sign,y+3,c[2]);
            P(x,y,c[6]);
        }
        void Sprig(int x,int y,int size,int sign)
        {
            for(int i=0;i<size;i++){
                int u=x+sign*(i*2),v=y-i+Math.Max(0,i-3);
                Line(u,v,u+sign*2,v-1,green[1]);
                Oval(u,v-1,2,1,green[3+(i%2)]);
                P(u-1,v-2,green[5]); P(u+1,v-1,green[4]);
                if((i%3)==0){P(u,v+1,green[2]); P(u-1,v+2,green[1]);}
            }
        }
        void Ivy(int x,int y,int n)
        {
            for(int i=0;i<n;i++)
            {
                int u=x+(int)(2*Math.Sin(i*.52));
                P(u,y+i,green[2]);
                if(i%3!=0)continue;
                int d=(i/3)%2==0?1:-1;
                Box(u+d-1,y+i,u+d+1,y+i+1,green[3]);
                P(u+d,y+i+2,green[1]);P(u+d-1,y+i,green[5]);
                if(i%2==0) P(u+d+1,y+i+1,green[4]);
            }
        }
        void Tree()
        {
            // Natural broad fork, twisting clockwise from the roots to the attic.
            Fill(ink,12,166, 25,159,43,157,53,149,54,141,41,122,36,117,19,110,
                31,104,52,115,57,114,61,104,55,89,44,80,27,76,13,65,17,58,
                37,64,57,70,60,56,34,29,24,10,39,14,56,35,68,39,71,19,88,17,
                86,37,103,33,125,17,142,22,132,36,104,48,97,63,99,76,112,71,
                124,58,132,40,139,49,137,69,126,82,105,93,102,111,108,121,
                117,119,133,106,146,104,130,126,117,136,114,144,120,153,135,157,
                155,165,131,174,42,174);
            Fill(bark[2],23,163,44,158,55,149,54,138,43,121,29,114,29,108,53,117,58,118,
                63,104,57,88,45,79,26,73,19,64,59,73,62,55,37,29,28,14,40,18,55,37,
                70,42,75,21,85,21,83,40,105,35,128,18,140,22,128,34,102,47,95,62,97,78,
                115,71,129,56,137,49,135,67,123,82,102,93,100,111,107,124,117,122,
                133,108,141,107,127,126,115,135,112,144,119,154,147,163,124,170,47,170);
            Fill(bark[3],29,164,49,157,59,148,59,136,50,121,59,126,68,109,60,84,61,77,66,65,
                64,47,78,43,86,47,88,68,86,82,102,80,91,95,91,111,100,127,103,140,112,157,
                121,164,106,159,92,141,75,140,66,159,56,165);
            Fill(bark[4],53,162,62,147,61,130,68,122,71,109,66,87,67,61,78,51,72,73,73,85,
                80,96,78,119,68,131,65,151);
            Fill(bark[1],94,163,96,151,89,129,86,115,90,113,98,132,108,140,110,154,120,162,100,152);
            Fill(bark[3],104,142,109,129,121,122,129,115,120,129,112,134,111,145,107,147);
            Fill(bark[4],80,56,95,41,124,28,104,41,95,49,88,67);
            Fill(bark[4],63,53,55,43,37,24,47,30,60,40,69,42,75,36,65,50);
            Fill(bark[3],64,86,52,77,31,71,24,65,44,69,62,75);
            Fill(bark[4],96,86,111,77,122,71,132,57,132,65,119,78,104,86);
            Stroke(bark[5],37,70,54,74,67,81,72,96,72,109,69,124,65,129,64,146,58,157,46,161);
            Stroke(bark[4],121,121,110,129,108,136);
            Stroke(bark[4],104,147,110,155,132,162);
            Stroke(bark[5],92,64,95,48,107,40,117,36);
            Stroke(bark[6],59,145,53,155,46,158,35,161);
            Stroke(bark[4],48,122,60,136,62,137);
            Stroke(bark[1],59,115,64,111,64,102,59,88,49,80);
            Stroke(bark[1],87,74,87,84,96,83,112,74);
            Stroke(bark[1],130,69,103,88,97,99,97,113,101,124);
            Stroke(bark[1],109,150,113,155,123,159);
            Stroke(bark[1],93,117,95,126,106,136);
            Stroke(bark[4],31,109,41,118,47,120);
            Stroke(bark[4],57,149,48,157,31,163);
            Stroke(bark[3],97,146,104,155,116,162);
            Stroke(bark[1],83,49,102,39,112,36);
            Stroke(bark[5],110,81,122,73,127,66);
            Stroke(bark[5],56,41,44,32,40,25);
            Stroke(bark[5],95,130,103,136,105,144,107,147);
            // Grain follows the turns of the fork instead of straight vertical planks.
            Stroke(bark[3],95,145,97,153,103,159,110,161);
            Stroke(bark[2],107,149,109,155,112,157,121,160);
            Stroke(bark[4],104,139,104,145,106,150,113,157,126,161);
            Stroke(bark[5],111,154,115,157,117,157);
            Stroke(bark[3],70,119,61,126,58,131,56,133);
            Stroke(bark[5],57,124,61,122,62,119);
            Stroke(bark[3],40,110,50,115,55,122);
            Stroke(bark[4],80,54,86,49,92,39,100,36);
            Stroke(bark[6],90,55,93,49,94,43,98,40);
            Stroke(bark[5],97,46,101,42,108,39);
            Stroke(bark[3],60,47,59,43,53,38);
            Stroke(bark[5],61,56,67,50,77,46);
            Stroke(bark[2],115,81,110,84,103,86,98,91);
            Stroke(bark[6],113,79,119,76,124,70);
            Stroke(bark[6],45,75,51,76,56,79);
            Stroke(bark[3],84,64,86,72,92,75);
            Stroke(bark[5],55,137,53,132,47,128);
            Stroke(bark[5],58,151,60,146,59,141);
            Stroke(bark[4],56,143,57,147,56,151,52,154);
            Stroke(bark[2],55,147,54,150,48,154);
            Stroke(bark[6],57,141,56,133,53,127);
        }

        // Small glazed oculi are recessed into the tree. Their deep jambs and pale highlights
        // are offset by one pixel rather than scaled so their frame stays legible at 1x.
        void RoundWindow(int x,int y,int r,bool top)
        {
            Oval(x+1,y+2,r+4,r+4,bark[1]);
            Oval(x,y,r+4,r+4,ink);
            Oval(x,y,r+3,r+3,bark[5]);
            Oval(x,y+1,r+3,r+2,bark[3]);
            Oval(x,y,r+1,r+1,ink);
            Oval(x,y,r,r,light[1]);
            Oval(x,y+1,r-1,r-1,light[3]);
            Oval(x-1,y+2,r-2,r-3,light[4]);
            Oval(x-2,y+2,Math.Max(1,r-4),Math.Max(1,r-4),light[5]);
            if (phase == 2)
            {
                Oval(x,y,r-1,r-1,roof[2]);
                Oval(x,y-1,r-1,r-2,roof[4]);
                Oval(x-1,y-2,r-2,r-3,roof[5]);
                Line(x-6,y+1,x-1,y-5,sky); Line(x-5,y+1,x,y-4,sky);
                Line(x,y+3,x+6,y-3,sky);
                Line(x+4,y+2,x+6,y,sky);
                Stroke(0xfff1ba,x-6,y-3,x-4,y-6,x-1,y-7);
                P(x+4,y-5,light[6]); P(x+5,y-4,light[6]);
            }
            if (top){
                Line(x,y-r,x,y+r,bark[2]);
                Line(x-r,y,x+r,y,bark[2]);
                Line(x-r+2,y-r+3,x-1,y,bark[2]);
                Line(x+r-2,y-r+3,x+1,y,bark[2]);
                P(x,y,bark[6]);
            } else {
                Line(x-r,y-2,x+r,y-2,bark[2]);
                Line(x-3,y-r,x-3,y+r,bark[2]);
                Line(x+3,y-r,x+3,y+r,bark[2]);
                Line(x,y-r,x,y-2,bark[2]);
            }
            P(x-2,y-r+1,light[6]); P(x-3,y-r+2,light[6]);
            Box(x-r-3,y+r,x+r+3,y+r+3,ink);
            Box(x-r-2,y+r,x+r+2,y+r+1,bark[5]);
            Line(x-r-1,y+r,x+r,y+r,bark[7]);
            P(x+r+1,y+r,bark[6]);
        }

        void MidBay()
        {
            // A protruding wooden bay with a verdigris cap on the bend of the trunk.
            Fill(ink,59,83,64,78,81,71,101,78,109,84,106,91,103,110,64,111,62,91);
            Fill(bark[3],61,83,82,73,106,84,102,107,66,107);
            Box(66,85,101,106,bark[4]);
            for(int y=87;y<107;y+=4){
                Line(65,y,102,y,bark[2]);Line(65,y+1,101,y+1,bark[5]);
            }
            Box(69,85,98,107,bark[2]);Line(69,87,69,105,bark[6]);
            for(int i=0;i<2;i++){
                int x=i==0?65:98;
                Box(x-1,86,x+4,105,bark[1]);Box(x,87,x+3,104,bark[3]);
                Line(x,86,x,103,bark[5]);Line(x+1,89,x+1,102,bark[4]);
                Box(x-1,102,x+4,104,bark[1]);Line(x-1,102,x+4,102,bark[5]);
                Box(x,105,x+3,108,bark[2]);
            }
            RoundWindow(84,94,9,false);
            Fill(ink,54,85,64,81,73,74,83,69,89,70,100,79,113,84,110,88,104,88,100,87,
                94,88,90,87,84,88,79,87,74,88,69,87,63,89,56,88);
            Fill(roof[2],56,85,65,81,74,75,83,70,88,71,99,80,111,84,109,86,93,86,84,85,71,86,61,87);
            Fill(roof[4],58,85,69,80,78,73,84,71,93,77,99,81,87,78,78,79);
            Stroke(roof[5],58,85,66,82,74,76,83,71,87,71,95,78,106,83);
            Stroke(roof[1],64,86,74,82,81,77,86,77,94,81,104,85);
            for(int i=0;i<6;i++){
                int x=58+i*8;
                int d=Math.Sign(x-81);
                Line(x,85,x-d*4,82,roof[1]);
                P(x+1,85,roof[5]); Line(x+2,85,x+6,85,roof[4]);
            }
            Stroke(bark[6],56,86,67,86,80,85,93,85,109,86);
            P(85,71,bark[8]);
            Oval(84,80,4,4,bark[0]);Oval(84,80,3,3,bark[6]); Oval(84,80,2,2,bark[3]);
            P(84,78,light[6]);P(84,79,light[5]);Line(83,80,85,80,light[4]);P(84,81,light[4]);
            Sprig(69,108,5,1);Sprig(102,107,7,-1);
            Ivy(101,106,9);
        }

        void Door()
        {
            const int x=79;
            Oval(x,139,18,18,bark[1]);
            Oval(x,140,17,17,bark[4]);
            Box(x-17,140,x+17,163,bark[4]);
            Oval(x,141,15,16,bark[2]);
            Box(x-15,141,x+15,163,bark[2]);
            Oval(x,141,14,15,bark[5]);Box(x-14,141,x+14,162,bark[6]);
            Oval(x,141,13,13,ink); Box(x-13,141,x+13,162,ink);
            Oval(x,141,11,12,light[3]);Box(x-11,141,x+11,161,light[4]);
            Oval(x,141,10,11,roof[2]);Box(x-10,141,x+10,161,roof[2]);
            for(int dx=-9;dx<=9;dx+=4){
                int y=dx*dx/18+132;
                Box(x+dx,y,x+dx+2,160,roof[3]);
                Line(x+dx,y+1,x+dx,159,roof[4]);
            }
            Box(x-10,151,x+10,153,roof[1]);
            Box(x-10,152,x+10,152,roof[5]);
            Oval(x,141,7,7,ink);
            Oval(x,141,6,6,bark[7]);
            Oval(x,141,5,5,bark[2]);
            Oval(x,141,4,4,light[3]);
            Oval(x-1,142,3,3,light[5]);
            Line(x-5,141,x+5,141,bark[3]);Line(x,136,x,146,bark[3]);
            P(x-2,139,light[6]);
            Oval(x+7,150,2,2,bark[0]); Oval(x+7,150,1,1,bark[6]);P(x+7,149,bark[8]);
            for(int i=0;i<2;i++){
                int dx=i==0?-16:16;
                Line(x+dx,142,x+dx,160,bark[6]);
                Box(x+dx-2,154,x+dx+2,162,bark[1]);
                Box(x+dx-1,154,x+dx+1,162,bark[5]);
                Line(x+dx-2,154,x+dx+2,154,bark[7]);
            }
            Box(x-13,160,x+13,163,ink);
            Box(x-12,161,x+12,162,bark[5]);Line(x-12,161,x+11,161,bark[7]);
            Line(x-15,163,x+15,163,bark[5]);
            Sprig(62,133,6,-1); Sprig(99,135,5,1);
            Ivy(57,130,9); Ivy(101,133,9);
            P(x-7,129,bark[7]);P(x-6,128,bark[8]);P(x-5,127,bark[7]);
            Line(x-10,132,x-9,130,bark[7]);P(x-12,134,bark[8]);
        }
        void Lamp(int x,int y,int start)
        {
            Line(x,start,x,y-6,bark[1]);
            for(int i=start+1;i<y-5;i+=4){P(x,i,bark[5]);P(x-1,i,bark[3]);}
            Oval(x,y-6,1,2,bark[1]); P(x,y-7,light[4]);
            Fill(ink,x-5,y-3,x,y-6,x+5,y-3,x+4,y+3,x+1,y+6,x-2,y+6,x-4,y+3);
            Box(x-3,y-3,x+3,y+2,light[2]); Box(x-2,y-2,x+2,y+3,light[4]);
            Box(x-1,y-2,x+1,y+3,light[5]); Box(x-1,y,x,y+2,light[6]);
            Line(x-2,y+4,x+2,y+4,bark[4]);
            Line(x-4,y-4,x+4,y-4,bark[6]);
            Line(x-1,y-5,x+1,y-5,bark[8]);P(x+2,y+3,bark[7]);
            P(x,y+5,light[2]); P(x,y+7,bark[6]);P(x,y+8,bark[3]);
            Line(x-5,y-3,x+5,y-3,ink);
            Line(x-4,y-4,x+4,y-4,roof[2]);
            Line(x-2,y-5,x+2,y-5,roof[4]);
            Line(x-2,y-4,x+2,y-4,roof[5]);
            Line(x-4,y-3,x+4,y-3,bark[7]);
            Line(x-3,y+4,x+3,y+4,bark[1]);
            Line(x-2,y+4,x+2,y+4,bark[6]);
            P(x-4,y-1,light[1]); P(x+4,y-1,light[1]);
            P(x,y+6,bark[5]); P(x,y+7,bark[1]);
            P(x,y+8,roof[5]); P(x-1,y+9,roof[4]); P(x+1,y+9,roof[3]);P(x,y+9,sky);P(x,y+10,roof[3]);
            if(phase==2) {
                Box(x-3,y-2,x+3,y-1,light[1]);Box(x-2,y-2,x+2,y+2,light[3]);
                P(x-1,y,light[6]);P(x-2,y+1,light[5]);
            }
        }
        void Pier(int x,int y)
        {
            Box(x-2,y-11,x+2,y,bark[0]);Box(x-1,y-10,x+1,y-1,bark[3]);
            Line(x-1,y-9,x-1,y-1,bark[6]);
            Line(x-2,y-7,x+2,y-7,bark[1]);
            Line(x-2,y-8,x+2,y-8,bark[6]);
            Box(x-2,y-12,x+2,y-10,ink);Box(x-1,y-12,x+1,y-11,bark[5]);Line(x-1,y-12,x+1,y-12,bark[7]);
        }
        void Rail(int x,int end,int y)
        {
            for(int i=x;i<end;i++){
                int d=i-x,n=end-x;
                int v=(16*d*(n-d)/(n*n));
                Box(i,y-10+v,i,y-8+v,rope[0]);
                P(i,y-9+v,rope[3]); if(i%3==1) P(i,y-10+v,rope[4]);
                if(i%6==0){Line(i,y-7+v,i,y-1,bark[2]);Line(i+1,y-7+v,i+1,y-1,bark[5]);}
            }
            Pier(x,y); Pier(end,y);
        }
        void Ladder(int x1,int y1,int x2,int y2)
        {
            for(int i=-5;i<=5;i+=10){
                for(int j=-1;j<=2;j++) Line(x1+i+j,y1,x2+i+j,y2,(j==-1||j==2)?rope[0]: j==1?rope[2]:rope[3]);
            }
            for(int y=y1+5;y<y2;y+=7){
                int x=x1+(x2-x1)*(y-y1)/(y2-y1);
                Box(x-7,y-1,x+7,y+2,rope[0]);Box(x-6,y,x+6,y+1,rope[2]);
                Line(x-5,y,x+5,y,rope[3]);
                for(int i=-5;i<=5;i+=10){Box(x+i,y-1,x+i+1,y+1,rope[2]);P(x+i,y-1,rope[4]);P(x+i+1,y,rope[4]);}
            }
        }
        void Deck(int a,int b,int y)
        {
            // Plank top is one pixel below the foot anchor. Each board has a thin underside.
            Fill(ink,a-2,y+2,a+1,y,b-1,y,b+1,y+2,b,y+6,b-4,y+8,a+3,y+8,a-1,y+6);
            Box(a,y+2,b,y+5,bark[3]);Box(a+2,y+6,b-2,y+6,bark[2]);
            Line(a+1,y+1,b-1,y+1,phase==0?0xc6a99a:bark[7]);Line(a+1,y+2,b-1,y+2,bark[5]);
            Line(a+1,y+3,b-1,y+3,bark[2]);
            Line(a+2,y+4,b-2,y+4,bark[4]);
            for(int i=a+2;i<b-3;i+=8+Rnd(6)){
                Line(i,y+1,i-1,y+2,bark[3]);P(i+1,y+1,bark[8]); P(i-1,y+3,bark[1]);
                Line(i+1,y+5,i+3+Rnd(3),y+5,bark[2]);P(i+1,y+4,bark[5]);
            }
            for(int i=a+5;i<=b-3;i+=17){
                Box(i-2,y+4,i+2,y+7,bark[1]); Box(i-1,y+4,i+1,y+6,bark[3]);
                P(i,y+5,bark[6]);P(i-1,y+4,bark[4]);
            }
            for(int s=-1;s<=1;s+=2){
                int x=s<0 ? a+2 : b-2;
                Box(x-2,y+2,x+2,y+5,bark[2]); Line(x-2,y+3,x+2,y+3,bark[5]);
                Line(x-2,y+1,x+2,y+1,bark[6]); P(x,y+4,bark[6]);
            }
        }
        void Crown()
        {
            // Long overhang to the left, a smaller amber rise to the right.
            Tuft(22,42,16,10,1,-1);
            Tuft(49,34,20,10,1,-1);
            Tuft(116,37,22,10,1,-1);
            Tuft(144,32,19,9,1,-1);
            Tuft(34,30,20,12,0);
            Tuft(90,22,22,10,1,0);
            Tuft(110,21,17,10,0);
            Tuft(134,26,16,10,0,0);
            Tuft(153,29,9,6,2,-1);
            Tuft(106,31,13,7,1,0);
            Tuft(120,28,12,7,0,1);
            Tuft(65,23,21,11,0);
            Tuft(81,17,15,8,1,1);
            Tuft(57,13,17,8,2);
            Tuft(34,19,13,7,0,1);
            Tuft(20,30,12,7,2);
            Tuft(10,41,7,5,0);
            Tuft(43,34,16,7,1);
            Tuft(49,23,11,6,0,1);
            Stroke(bark[1],22,44,26,38,36,33,45,31,52,34);
            Stroke(bark[4],27,40,35,35,43,34);
            Stroke(bark[2],125,40,131,35,139,36,151,33);
            Stroke(bark[4],130,37,138,37,143,36);
            Leaf(25,42,foliage[0][4],foliage[0][1]);
            Leaf(33,39,foliage[0][3],foliage[0][1]);
            Leaf(48,38,foliage[1][4],foliage[1][1]);
            Leaf(52,40,foliage[1][3],foliage[1][2]);
            Leaf(141,40,foliage[0][5],foliage[1][2]);
            Leaf(148,37,foliage[1][5],foliage[1][3]);
            Leaf(106,37,foliage[0][3],foliage[1][1]);
            Oval(92,33,7,4,foliage[1][0]);
            Leaf(90,33,foliage[1][2],foliage[1][1]);
            Leaf(94,31,foliage[1][3],foliage[1][1]);
            Leaf(86,32,foliage[1][4],foliage[1][2]);
            Leaf(96,34,foliage[1][2],foliage[1][1]);
            Leaf(87,30,foliage[1][3],foliage[1][1]);
            Maple(38,30,foliage[2][5],foliage[0][3],foliage[2][7]);
            Maple(119,36,foliage[0][5],foliage[1][3],foliage[2][7]);
            Maple(11,44,foliage[1][5],foliage[1][3],foliage[0][6]);
            Maple(88,23,foliage[1][4],foliage[1][2],foliage[0][6]);
            Leaf(61,7,foliage[2][7],foliage[2][5]);
        }
        void Understory()
        {
            Tuft(133,88,17,10,1,-1);
            Tuft(147,80,15,10,0);
            Tuft(155,87,8,6,1);
            Tuft(124,84,10,6,2,-1);
            Maple(152,87,foliage[2][5],foliage[0][3],foliage[2][7]);
            Tuft(21,118,13,8,1);
            Tuft(12,124,8,6,0);
            Tuft(37,121,10,7,0,-1);
            Tuft(118,122,10,6,1,-1);
            Tuft(107,125,8,5,0);
            Tuft(26,72,12,7,0,-1);
            Tuft(42,74,9,6,1,-1);
        }
        void Roots()
        {
            Fill(ink,12,169,45,161,82,160,142,165,156,170,130,172,120,178,106,175,98,177,
                80,173,65,178,47,175,35,177,27,172);
            Fill(bark[2],26,169,55,164,132,166,146,170,129,171,119,176,105,173,98,175,
                80,172,65,177,49,174,36,175);
            Stroke(bark[4],43,169,55,175,64,175,76,171);
            Stroke(bark[3],107,172,120,175,133,170);
            Stroke(bark[3],32,171,37,174,53,170);
            Stroke(bark[1],77,172,64,174,59,172);
            Stroke(bark[1],100,171,119,174,103,173);
        }
        public byte[] Render()
        {
            Tree();
            Understory();
            Door();
            MidBay();
            RoundWindow(73,43,9,true);
            Crown();
            Lamp(153,56,36);
            Lamp(16,90,62);
            Lamp(139,141,115);

            Rail(25,47,59);Rail(102,123,59);
            Rail(45,68,111);Rail(111,132,111);
            Rail(36,55,163);Rail(107,131,163);
            Roots();
            Deck(19,143,Seats[9]);Deck(14,149,Seats[5]);Deck(8,160,Seats[1]);
            Ladder(Rails[2],Seats[9],Rails[3],Seats[5]);
            Ladder(Rails[0],Seats[5],Rails[1],Seats[1]);
            Ivy(38,59,14);Ivy(29,63,11);
            Ivy(117,59,14);Ivy(53,111,17);Ivy(126,110,13);
            Ivy(20,164,14);Ivy(48,165,12);Ivy(121,164,13);Ivy(143,164,10);
            Sprig(18,59,7,1);Sprig(22,60,3,-1);Sprig(125,60,5,-1);
            Sprig(47,112,8,1);Sprig(112,112,8,1);Sprig(48,113,4,-1);
            Sprig(34,163,6,1);Sprig(100,163,5,1);Sprig(122,164,7,1);Sprig(148,164,6,-1);
            Sprig(61,164,5,-1);Sprig(9,165,3,1);
            SmallLeaf(8,98,0,1);SmallLeaf(14,145,1,-1);SmallLeaf(157,120,0,-1);
            SmallLeaf(6,70,1,1);SmallLeaf(147,98,1,1);SmallLeaf(156,148,2,1);
            SmallLeaf(39,87,0,-1);SmallLeaf(130,52,2,-1);
            for(int i=0;i<5;i++) {
                int x=34+i*19;
                int y= (i%2==0?162:110);
                P(x,y,foliage[2][6]);P(x+1,y,foliage[1][5]); P(x+2,y-1,foliage[0][5]);
            }
            // Keep the left middle foot contact solid when a fractional
            // desktop scale rounds the sample left and up by one texel.
            P(Seats[4]-1,Seats[5]-1,foliage[1][5]);
            Glow(73,43,26,78); Glow(84,94,26,80);Glow(79,141,27,77);
            Glow(153,56,24,116); Glow(16,90,26,120);Glow(139,141,30,136);
            var output = new byte[W*H*4];
            for(int i=0;i<pixels.Length;i++)
            {
                var c=pixels[i];
                if(c==0) continue;
                output[4*i]=(byte)(c&255);
                output[4*i+1]=(byte)((c>>8)&255);
                output[4*i+2]=(byte)(c>>16);
                output[4*i+3]=255;
            }
            return output;
        }
    }
}
