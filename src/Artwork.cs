using System;
using System.Drawing;
using System.Drawing.Drawing2D;

// Local vector artwork. Coordinates are in a 64-unit square.
internal static class Artwork {
    internal static GraphicsPath Round(RectangleF box, float radius) {
        var p = new GraphicsPath();
        float d = Math.Min(radius * 2, Math.Min(box.Width,box.Height));
        p.AddArc(box.Left,box.Top,d,d,180,90);
        p.AddArc(box.Right-d,box.Top,d,d,270,90);
        p.AddArc(box.Right-d,box.Bottom-d,d,d,0,90);
        p.AddArc(box.Left,box.Bottom-d,d,d,90,90);
        p.CloseFigure();
        return p;
    }
    static Color Hex(string hex) => ColorTranslator.FromHtml("#"+hex);
    static void Fill(Graphics g,string color,int x,int y,int width,int height) {
        using(var b=new SolidBrush(Hex(color))) g.FillRectangle(b,x,y,width,height);
    }
    static void Disc(Graphics g,string color,int x,int y,int d) {
        using(var b=new SolidBrush(Hex(color))) g.FillEllipse(b,x,y,d,d);
    }
    static void Ridge(Graphics g,string color,params int[] xy) {
        var points=new Point[xy.Length/2];
        for(int i=0;i<points.Length;i++) points[i]=new Point(xy[i*2],xy[i*2+1]);
        using(var b=new SolidBrush(Hex(color))) g.FillPolygon(b,points);
    }
    static void Coast(Graphics g) {
        Disc(g,"FFF5BA",36,11,15);
        Ridge(g,"67B6A1",0,32, 12,24, 34,37, 52,28, 65,31, 65,65, 0,65);
        Ridge(g,"328F81",0,24, 13,31, 27,41, 42,43, 64,32, 65,65, 0,65);
        Fill(g,"80D5C3",0,42,64,23);
        Ridge(g,"FFF1B7",38,42, 51,42, 41,45, 49,46, 30,49, 40,51, 22,56,
            36,59, 16,64, 7,64, 26,59, 14,56, 34,51, 25,49, 43,46, 37,45);
        Ridge(g,"12685E",0,37, 24,45, 0,52);
        Ridge(g,"064944",64,36, 45,49, 35,55, 10,65, 65,65);
        for(int i=0;i<3;i++){
            int x=3+6*i,y=20+7*i;
            Ridge(g,"0B514D",x,y,x+5,y+16,x+2,y+15,x+7,y+22,x-7,y+22,x-2,y+15,x-5,y+16);
        }
    }
    static void Skyline(Graphics g) {
        Disc(g,"FFE1BD",10,13,16);
        Fill(g,"9678C9",0,35,64,30);
        Fill(g,"9678C9",20,26,11,20);
        Fill(g,"9678C9",50,22,10,22);
        Ridge(g,"59449C",29,17,43,10,43,64,29,64);
        Ridge(g,"362878",43,10,50,17,50,64,43,64);
        Fill(g,"6851AD",3,31,13,34);
        Fill(g,"372974",16,38,16,27);
        Fill(g,"261E59",43,43,22,22);
        Fill(g,"241D58",0,51,22,14);
        for(int i=0;i<3;i++) {
            Fill(g,"A8A1F8",32+4*i,21,2,16);
            Fill(g,"FFC99C",6+4*i,35,2,3);
            Fill(g,"A8A1F8",6+4*i,42,2,3);
            Fill(g,"A8A1F8",19+4*i,43,2,14);
            Fill(g,"FFD2A2",47+5*i,48,3,3);
            Fill(g,"B299EE",47+5*i,55,3,3);
        }
    }
    internal static Bitmap Profile(bool personal,int size) {
        // Supersampling keeps the edges clean at fractional Windows scale factors.
        using(var art=new Bitmap(3*size,3*size))
        using(var g=Graphics.FromImage(art))
        using(var clip=Round(new RectangleF(0,0,64,64),17))
        using(var sky=new LinearGradientBrush(new Point(0,0),new Point(0,44),
            Hex(personal?"60D4CD":"8584ED"),Hex(personal?"FFF3C6":"FFC0A8"))) {
            g.ScaleTransform(art.Width/64f,art.Width/64f);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.SetClip(clip);
            g.FillRectangle(sky,0,0,64,64);
            if(personal) Coast(g); else Skyline(g);
            var bitmap=new Bitmap(size,size);
            using(var target=Graphics.FromImage(bitmap)){
                target.InterpolationMode=InterpolationMode.HighQualityBicubic;
                target.PixelOffsetMode=PixelOffsetMode.HighQuality;
                target.DrawImage(art,new Rectangle(0,0,size,size));
            }
            return bitmap;
        }
    }
}
